using OpenSquare.Core.Localization;
using OpenSquare.Core.Multiplayer;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// The session's chat (issue #805, docs/MULTIPLAYER.md "Chat"): the lines
    /// heard, a field and a send button; used by the lobby and by the city's
    /// chat panel. Everything another player wrote is shown as plain text.
    /// </summary>
    public sealed class ChatView : VisualElement
    {
        readonly LobbyController m_Controller;
        readonly ScrollView m_Lines;
        readonly TextField m_Field;
        readonly Label m_Error;

        /// <summary>The field has the keyboard.</summary>
        public bool Typing { get; private set; }

        public ChatView(LobbyController controller)
        {
            m_Controller = controller;
            AddToClassList("os-col");
            AddToClassList("os-chat");
            m_Lines = new ScrollView(ScrollViewMode.Vertical);
            m_Lines.AddToClassList("os-chat-lines");
            Add(m_Lines);
            m_Error = Ui.Raw(string.Empty, "os-note");
            m_Error.SetShown(false);
            Add(m_Error);

            var row = Ui.Box("os-row");
            m_Field = new TextField { maxLength = ChatText.MaxChars };
            m_Field.AddToClassList("os-grow");
            Ui.LocaliseTooltip(m_Field, "Click a player's line to write to them privately, or type /w and a name. Type /mute and a name to hide that player's lines here, /unmute to show them again.");
            m_Field.RegisterCallback<KeyDownEvent>(OnKey, TrickleDown.TrickleDown);
            m_Field.RegisterCallback<FocusInEvent>(_ => Typing = true);
            m_Field.RegisterCallback<FocusOutEvent>(_ => Typing = false);
            row.Add(m_Field);
            // TRANSLATORS: A button label in the chat view. Short text: keep the translation short too
            row.Add(Ui.Button("Send", Send));

            // A dedicated server has no player to speak as.
            row.SetShown(controller.LocalPlayer >= 0);
            Add(row);

            RegisterCallback<AttachToPanelEvent>(_ =>
            {
                m_Controller.Chat.Added -= OnAdded;
                m_Controller.Chat.Added += OnAdded;
                Fill();
            });
            RegisterCallback<DetachFromPanelEvent>(_ => m_Controller.Chat.Added -= OnAdded);
        }

        /// <summary>Puts the keyboard in the field, once the layout is done.</summary>
        public void FocusField() => m_Field.schedule.Execute(() => m_Field.Focus());

        public void BlurField() => m_Field.Blur();

        void Fill()
        {
            m_Lines.Clear();
            foreach (ChatMessage message in m_Controller.Chat.Messages) AddLine(message);
            ScrollToEnd();
        }

        void OnAdded(ChatMessage message)
        {
            AddLine(message);
            while (m_Lines.contentContainer.childCount > ChatLog.MaxMessages) m_Lines.contentContainer.RemoveAt(0);
            ScrollToEnd();
        }

        void AddLine(ChatMessage message)
        {
            Label line = Ui.Raw(message.Line, "os-wrap", "os-chat-line");
            line.enableRichText = false;   // another player wrote it: no markup
            if (message.IsPrivate) line.AddToClassList("os-chat-private");
            if (!message.Own && m_Controller.LocalPlayer >= 0)
            {
                // A click on someone's line starts a private message to them.
                line.AddToClassList("os-chat-answerable");
                int player = message.Player;
                line.RegisterCallback<ClickEvent>(_ => StartPrivate(player, message.Name));
            }
            m_Lines.Add(line);
        }

        /// <summary>The player whose line was clicked, and the name put in the field for them (#1069 F40): the message goes to that number.</summary>
        int m_PrivateTo = -1;
        string m_PrivateName;

        void StartPrivate(int player, string name)
        {
            LobbyPlayer to = m_Controller.State?.Player(player);
            if (to == null) return;
            m_PrivateTo = player;
            m_PrivateName = to.Name;
            m_Field.value = ChatPrivate.Prefix(to.Name);
            m_Field.Focus();
            m_Field.schedule.Execute(() => m_Field.SelectRange(m_Field.value.Length, m_Field.value.Length));
        }

        void ScrollToEnd() => m_Lines.schedule.Execute(() => m_Lines.scrollOffset = new Vector2(0, float.MaxValue)).ExecuteLater(20);

        void Send()
        {
            if (string.IsNullOrWhiteSpace(m_Field.value)) return;
            if (ChatMute.TryParse(m_Field.value, out bool muted, out string who))
            {
                Mute(muted, who);
                return;
            }

            if (ChatPrivate.TryParse(m_Field.value, out string toName, out string privateText))
            {
                SendPrivate(toName, privateText);
                return;
            }

            string why = m_Controller.Say(m_Field.value);
            m_Error.text = why == null ? string.Empty : Translations.T(why);
            m_Error.SetShown(why != null);
            if (why == null) m_Field.value = string.Empty;
        }

        /// <summary>"/w Name text": the text goes to that player only (issue #805).</summary>
        void SendPrivate(string toName, string text)
        {
            LobbyPlayer player = Addressee(toName, out bool ambiguous);
            string why = player == null ? NoSuchName(ambiguous)
                : player.Number == m_Controller.LocalPlayer ? Translations.Mark("You cannot send a private message to yourself.")
                : m_Controller.SayPrivately(player.Number, text);
            if (why == null)
            {
                m_Field.value = ChatPrivate.Prefix(player.Name);
                m_PrivateTo = player.Number;
                m_PrivateName = player.Name;
            }

            m_Error.text = why == null ? string.Empty : Translations.T(why);
            m_Error.SetShown(why != null);
        }

        /// <summary>
        /// Who a typed name is (#1069 F40): the player whose line was clicked while the
        /// field still names them as it was filled in, else the one player with that name.
        /// </summary>
        LobbyPlayer Addressee(string name, out bool ambiguous)
        {
            ambiguous = false;
            LobbyPlayer clicked = m_PrivateTo >= 0 ? m_Controller.State?.Player(m_PrivateTo) : null;
            if (clicked != null && string.Equals(name, m_PrivateName, System.StringComparison.Ordinal) && string.Equals(clicked.Name, m_PrivateName, System.StringComparison.Ordinal))
            {
                return clicked;
            }

            return ChatMute.Resolve(m_Controller.State, name, out ambiguous);
        }

        static string NoSuchName(bool ambiguous) => ambiguous
            ? Translations.Mark("More than one player has that name: click one of their lines instead.")
            : Translations.Mark("No player in the lobby has that name.");

        /// <summary>"/mute Name" or "/unmute Name": this machine hides, or shows again, that player's lines (issue #805).</summary>
        void Mute(bool muted, string who)
        {
            LobbyPlayer player = Addressee(who, out bool ambiguous);
            string why = player == null ? NoSuchName(ambiguous)
                : player.Number == m_Controller.LocalPlayer ? Translations.Mark("You cannot mute yourself.")
                : null;
            if (why == null)
            {
                m_Controller.Chat.SetMuted(player.Number, muted);
                m_Field.value = string.Empty;
            }

            m_Error.text = why == null
                ? Translations.T(muted ? "{0} is muted here." : "{0} is heard again.", player.Name)
                : Translations.T(why);
            m_Error.SetShown(true);
        }

        void OnKey(KeyDownEvent e)
        {
            if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter)
            {
                Send();
            }
            else if (e.keyCode == KeyCode.Escape)
            {
                m_Field.Blur();
            }
            else
            {
                return;
            }

            e.StopImmediatePropagation();
            m_Field.focusController?.IgnoreEvent(e);
        }
    }
}
