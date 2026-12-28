using System;
using System.Collections.Generic;
using System.Linq;
using OpenSquare.Commands;
using OpenSquare.Core.Advisors;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Notifications;
using OpenSquare.Core.Pictures;
using OpenSquare.Presentation.Cameras;
using OpenSquare.Presentation.Thumbnails;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// The toast layer (issues #473, #474, #475; docs/UI.md, "Toasts and
    /// advisor cards"): what needs the player now, top centre under the status
    /// bar, three at most, the rest waiting in a queue (<see cref="ToastQueue"/>);
    /// everything also stays in the notifications feed. Urgent notices
    /// (<see cref="ToastRules"/>) become toasts by themselves; the rest of
    /// the game says short things through the calls here.
    /// <code>
    /// Toasts.Show(Translations.T("Undone"));
    /// Toasts.Status("my.status", Translations.T("Waiting for Ana…")); // stays while set
    /// Toasts.Status("my.status", null);                               // gone
    /// </code>
    /// </summary>
    public static class Toasts
    {
        static ToastHud s_Host;

        /// <summary>Whether the layer is up (in a city). Without it, say it another way.</summary>
        public static bool Available => s_Host != null;

        /// <summary>
        /// A short message (already translated) for a few seconds. The same
        /// text again, or the same <paramref name="key"/>, only counts up one
        /// toast. False when the layer is not up: nothing was shown.
        /// </summary>
        public static bool Show(string translatedText, string key = null, string detail = null)
        {
            if (s_Host == null || string.IsNullOrEmpty(translatedText)) return false;
            s_Host.AddMessage(translatedText, key, detail);
            return true;
        }

        /// <summary>
        /// A line that stays while something is so (connecting, waiting for a
        /// player), above the toasts; null or empty takes it down. False when
        /// the layer is not up.
        /// </summary>
        public static bool Status(string id, string translatedText)
        {
            if (s_Host == null) return false;
            s_Host.SetStatus(id, translatedText);
            return true;
        }

        /// <summary>Set by the HUD: opens the notifications feed (the "N more" chip).</summary>
        public static Action OpenFeed;

        /// <summary>Set by the HUD while the paused banner is up under the status bar, so the toasts sit below it.</summary>
        public static bool UnderBanner;

        internal static void Attach(ToastHud host) => s_Host = host;

        internal static void Detach(ToastHud host)
        {
            if (s_Host == host) s_Host = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            s_Host = null;
            OpenFeed = null;
            UnderBanner = false;
        }
    }

    /// <summary>
    /// Draws the toasts: the cards of the queue, in the toasts slot of the
    /// layout (<see cref="HudSlot.Toasts"/>). Presentation only.
    /// </summary>
    public sealed class ToastHud : MonoBehaviour
    {
        public const string PanelId = "toasts";

        readonly ToastQueue m_Queue = new ToastQueue();
        readonly List<KeyValuePair<string, string>> m_Status = new List<KeyValuePair<string, string>>();
        VisualElement m_Root;
        int m_Drawn = -1;
        int m_WaitingDrawn = -1;
        bool m_StatusChanged;
        bool m_BannerDrawn;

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
            if (FindAnyObjectByType<RtsCameraController>() == null || FindAnyObjectByType<ToastHud>() != null) return;
            new GameObject("Toasts").AddComponent<ToastHud>();
        }

        void Start()
        {
            m_Root = Ui.Box("os-toast-stack");
            m_Root.pickingMode = PickingMode.Ignore;
            HudLayout.Place(m_Root, HudSlot.Toasts);
            HudRegistry.Register(new HudPanel { Id = PanelId, Root = m_Root });
            Toasts.Attach(this);
            NotificationFeed.Posted += OnPosted;
            NotificationFeed.Cleared += m_Queue.Clear;
            Translations.Changed += Redraw;
        }

        void OnDestroy()
        {
            Toasts.Detach(this);
            NotificationFeed.Posted -= OnPosted;
            NotificationFeed.Cleared -= m_Queue.Clear;
            Translations.Changed -= Redraw;
        }

        void Redraw() => m_Drawn = -1;

        // ------------------------------------------------------------------ what becomes a toast

        void OnPosted(Notification n)
        {
            UserSettings settings = UserSettings.Current;
            if (!ToastRules.IsUrgent(n.Importance, settings.TimelineMinimum, settings.IsAdvisorMuted(n.Area), NotificationFeed.IsSnoozed(n))) return;
            if (n.MessageId == "Achievement unlocked: {0}") return; // celebrated by its own banner
            m_Queue.Add(new Toast
            {
                Key = NotificationFeed.KeyOf(n),
                NotificationId = n.Id,
                Importance = n.Importance,
                Area = n.Area,
                Source = n.Source,
                Title = n.Title,
                Body = n.Body,
                HasLocation = n.HasLocation,
                Actions = n.Actions,
            }, Time.unscaledTimeAsDouble);
        }

        internal void AddMessage(string text, string key, string detail)
        {
            m_Queue.Add(new Toast
            {
                Key = key ?? "m:" + text,
                Importance = Importance.Info,
                Area = NotificationArea.General,
                Title = text,
                Body = detail ?? string.Empty,
            }, Time.unscaledTimeAsDouble);
        }

        internal void SetStatus(string id, string text)
        {
            int at = m_Status.FindIndex(s => s.Key == id);
            if (string.IsNullOrEmpty(text))
            {
                if (at < 0) return;
                m_Status.RemoveAt(at);
            }
            else if (at < 0)
            {
                m_Status.Add(new KeyValuePair<string, string>(id, text));
            }
            else if (m_Status[at].Value != text)
            {
                m_Status[at] = new KeyValuePair<string, string>(id, text);
            }
            else
            {
                return;
            }

            m_StatusChanged = true;
        }

        // ------------------------------------------------------------------ drawing

        void Update()
        {
            if (m_Root == null) return;
            // The HUD clears the registry when a city closes; put the layer back if it was cleared while this scene runs.
            if (!HudRegistry.Panels.Any(p => p.Id == PanelId)) HudRegistry.Register(new HudPanel { Id = PanelId, Root = m_Root });
            m_Queue.Update(Time.unscaledTimeAsDouble);
            if (m_BannerDrawn != Toasts.UnderBanner)
            {
                m_BannerDrawn = Toasts.UnderBanner;
                m_Root.EnableInClassList("os-toast-stack--low", m_BannerDrawn);
            }

            if (m_Queue.Version == m_Drawn && m_Queue.Waiting == m_WaitingDrawn && !m_StatusChanged) return;
            m_Drawn = m_Queue.Version;
            m_WaitingDrawn = m_Queue.Waiting;
            m_StatusChanged = false;
            Rebuild();
        }

        void Rebuild()
        {
            m_Root.Clear();
            foreach (KeyValuePair<string, string> s in m_Status)
            {
                var chip = Ui.Box("os-panel", "os-toast-status");
                chip.pickingMode = PickingMode.Ignore;
                Label line = Ui.Raw(s.Value, "os-wrap");
                line.enableRichText = false; // it may show names other players chose
                chip.Add(line);
                m_Root.Add(chip);
            }

            foreach (Toast toast in m_Queue.Shown) m_Root.Add(Card(toast));
            if (m_Queue.Waiting > 0)
            {
                var more = Ui.Plain(new Button(() => Toasts.OpenFeed?.Invoke()));
                more.AddToClassList("os-toast-more");
                more.text = "+" + m_Queue.Waiting;
                // TRANSLATORS: A tooltip in the toast hud. {0} is the count
                more.tooltip = Translations.N(m_Queue.Waiting, "{0} more notice, in the notifications", "{0} more notices, in the notifications");
                m_Root.Add(more);
            }
        }

        VisualElement Card(Toast toast)
        {
            var card = Ui.Box("os-panel", "os-toast-card", ImportanceClass(toast.Importance));
            card.RegisterCallback<PointerEnterEvent>(_ => toast.Held = true);
            card.RegisterCallback<PointerLeaveEvent>(_ => toast.Held = false);
            if (!string.IsNullOrEmpty(toast.Body)) card.tooltip = toast.Body; // the words, on mouse-over (#470)

            card.Add(NoticeCards.Portrait(toast.Source, toast.Area, toast.Importance));

            var words = Ui.Box("os-col", "os-grow");
            Label title = Ui.Raw(toast.Count > 1 ? toast.Title + " ×" + toast.Count : toast.Title, "os-toast-title");
            words.Add(title);
            card.Add(words);

            Notification? notice = toast.NotificationId > 0 ? NoticeCards.Find(toast.NotificationId) : (Notification?)null;
            var buttons = Ui.Box("os-row", "os-toast-buttons");
            if (toast.HasLocation && notice.HasValue)
            {
                Notification n = notice.Value;
                buttons.Add(NoticeCards.GoToButton(n, () => m_Queue.Dismiss(toast)));
            }

            foreach (NoticeAction action in toast.Actions)
            {
                buttons.Add(NoticeCards.FixButton(action, () => m_Queue.Dismiss(toast)));
            }

            // TRANSLATORS: A button label in the toast hud, beside the close icon. Short text: keep the translation short too
            buttons.Add(Ui.IconButton(IconKind.Close, "Close", () => m_Queue.Dismiss(toast), "os-quiet"));
            card.Add(buttons);
            return card;
        }

        static string ImportanceClass(Importance importance) => importance switch
        {
            Importance.Critical => "os-toast--critical",
            Importance.Warning => "os-toast--warning",
            Importance.Notable => "os-toast--notable",
            _ => "os-toast--info",
        };
    }

    /// <summary>
    /// Pieces shared by the toasts and the notifications feed (issues #474,
    /// #475): an advisor's portrait, "Go to" and the fix buttons.
    /// </summary>
    public static class NoticeCards
    {
        /// <summary>The id an advisor's picture has (lane C2, <see cref="PictureIds.Advisor"/>): "advisor:finance", the area in lower case.</summary>
        public static string AdvisorPictureId(NotificationArea area) => PictureIds.Advisor(area.ToString().ToLowerInvariant());

        /// <summary>The notification with this id, if the feed still has it.</summary>
        public static Notification? Find(long id)
        {
            IReadOnlyList<Notification> items = NotificationFeed.Items;
            for (int i = items.Count - 1; i >= 0; i--)
            {
                if (items[i].Id == id) return items[i];
                if (items[i].Id < id) break;
            }

            return null;
        }

        /// <summary>
        /// Who or what a notice is about, as a picture: the advisor's face
        /// when an advisor spoke (<c>advisor:&lt;area&gt;</c> from the thumbnail
        /// service, a Lucide icon until it is made or when it cannot be), else
        /// the area's pictogram.
        /// </summary>
        public static VisualElement Portrait(string source, NotificationArea area, Importance importance, bool small = false)
        {
            bool advisor = AdvisorBoard.IsAdvisorSource(source, out NotificationArea advisorArea);
            VisualElement frame = Ui.Box("os-toast-pic");
            frame.pickingMode = small ? PickingMode.Position : PickingMode.Ignore; // the feed's face has a tooltip
            if (small) frame.AddToClassList("os-toast-pic--small");
            var icon = new Icon(advisor ? Timeline.AreaIcon(advisorArea) : Timeline.ImportanceIcon(importance)).Classes(small ? "os-icon-sm" : "os-lead-lg");
            frame.Add(icon);
            if (!advisor) return frame;

            frame.AddToClassList("os-toast-face");
            AskFace(AdvisorPictureId(advisorArea), frame, icon);
            return frame;
        }

        // The one place that asks for an advisor's picture: shows it when there is one, else the Lucide icon stays.
        static void AskFace(string id, VisualElement frame, VisualElement icon)
        {
            void Show(Texture2D picture)
            {
                if (picture == null) return;
                icon.SetShown(false);
                frame.style.backgroundImage = new StyleBackground(Background.FromTexture2D(picture));
            }

            if (PictureSources.Ask(id, Show, out Texture2D now) == PictureAnswer.Ready) Show(now);
        }

        /// <summary>"Go to": moves the camera to where it happened, like a click on the feed's entry.</summary>
        public static Button GoToButton(Notification n, Action done)
        {
            var button = Ui.Plain(new Button(() =>
            {
                UnityEngine.Object.FindAnyObjectByType<RtsCameraController>()?.JumpTo(n.Location);
                done?.Invoke();
            }));
            button.AddToClassList("os-icon-button");
            button.Add(new Icon("map-pin"));
            // TRANSLATORS: A tooltip in the notice cards. Short text: keep the translation short too
            button.tooltip = Translations.T("Go to");
            button.RegisterCallback<ClickEvent>(e => e.StopPropagation());
            return button;
        }

        /// <summary>A fix button: opens the panel or tool the advisor proposes.</summary>
        public static Button FixButton(NoticeAction action, Action done)
        {
            string label = Translations.T(action.Label);
            var button = Ui.Plain(new Button(() =>
            {
                Run(action);
                done?.Invoke();
            }));
            button.AddToClassList("os-toast-fix");
            button.text = label;
            button.tooltip = label;
            button.RegisterCallback<ClickEvent>(e => e.StopPropagation());
            return button;
        }

        /// <summary>Does what a notice's fix says. A panel already open stays open.</summary>
        public static void Run(NoticeAction action)
        {
            if (action.Kind == NoticeActionKind.OpenLine)
            {
                if (int.TryParse(action.Target, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int number)) LinesPanel.WantedLine = number;
                action = NoticeAction.Panel("transport.lines.panel", action.Label);
            }

            if (action.Kind == NoticeActionKind.SplitLine) // #1816
            {
                if (int.TryParse(action.Target, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int line)) CommandQueue.Enqueue(new SplitBusLineCommand(line));
                return;
            }

            if (action.Kind != NoticeActionKind.OpenPanel) return;
            HudTool tool = HudRegistry.Tools.FirstOrDefault(t => t.Id == action.Target);
            if (tool != null && !tool.IsActive()) tool.Toggle();
        }

        /// <summary>The fix buttons of a notice in a row, or null when it has none; used by the feed.</summary>
        public static VisualElement Fixes(in Notification n)
        {
            if (n.Actions.Length == 0) return null;
            var row = Ui.Box("os-row", "os-wrap-items");
            foreach (NoticeAction action in n.Actions) row.Add(FixButton(action, null));
            return row;
        }
    }
}
