using Unity.Entities;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// A network piece's editing page (Upgrade, Electrification, Features;
    /// issue #435) kept across the card's refreshes like the junction and lane
    /// editors (#483): its scope row and buttons are made only when what it
    /// offers changes (<see cref="Reshape"/>), and otherwise updated in place,
    /// so a click is never lost to a refresh that rebuilt the button under the
    /// pointer.
    /// </summary>
    sealed class KeptPage
    {
        internal readonly VisualElement Root = new VisualElement();
        internal readonly ScopeRow Scope = new ScopeRow();

        /// <summary>Where the page's buttons go; cleared by <see cref="Reshape"/>.</summary>
        internal readonly VisualElement Body = new VisualElement();

        readonly Label m_Note = Ui.Raw(string.Empty, "os-note");
        string m_Shape;

        internal KeptPage()
        {
            Root.Add(Scope.Root);
            Root.Add(Body);
            Root.Add(m_Note);
        }

        /// <summary>
        /// True when the page offers something else now (<paramref name="shape"/>
        /// names what: the piece and its choices), so its buttons must be made
        /// again; the body is cleared for them.
        /// </summary>
        internal bool Reshape(string shape)
        {
            if (shape == m_Shape) return false;
            m_Shape = shape;
            Body.Clear();
            return true;
        }

        /// <summary>Updates the scope row and the note (null: none) and puts the page on the card's current tab.</summary>
        internal void Show(EntityManager em, InspectView view, string note)
        {
            Scope.Refresh(em);
            m_Note.text = note ?? string.Empty;
            m_Note.style.display = string.IsNullOrEmpty(note) ? DisplayStyle.None : DisplayStyle.Flex;
            view.Keep(Root);
        }
    }
}
